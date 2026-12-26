using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Items;
using ConsoleGame.Diagnostics.Models.Stats.Merchant;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class EquipmentProgressionReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, int selectionSeed, decimal? enchantBudgetPerFloor)
    {
        Console.WriteLine("================ EQUIPMENT PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Samples: {iterations:N0}; levels: 1-{maximumLevel}; template selection seed: {selectionSeed}");

        Console.WriteLine("Metric triples are min/mean/max unless noted; dash indicates unavailable observations.");
        Console.WriteLine("Fresh gear; no combat, wear, curses, runes, reforge or persistence.");
        Console.WriteLine("Weapon paths start with the same free level-1 weapon.");
        Console.WriteLine("Both paths buy the same highest-tier roll whenever a new compatible template tier appears.");
        Console.WriteLine("Enchant path makes one attempt on a floor with no new compatible template tier, if weapon level is below player level.");
        Console.WriteLine("Failed attempts cost gold. No retries or automatic catch-up.");
        Console.WriteLine("New tiers always replace the old weapon, even if weaker.");

        var allowance = enchantBudgetPerFloor.HasValue ? enchantBudgetPerFloor.Value.ToString("F2") : "unrestricted (cost tracked)";

        Console.WriteLine($"Enchant allowance per floor: {allowance}.");
        Console.WriteLine("Purchases unrestricted; sale proceeds credited. Not a campaign cash-flow simulation.");
        Console.WriteLine("Hybrid weapons qualify for both weapon paths; starter weapons use exact damage type.");
        Console.WriteLine("Merchant stock is independently sampled and does not constrain weapon progression paths.");
        Console.WriteLine("Armor benchmarks use highest available or random eligible equipment per slot.");
        Console.WriteLine("Armor contribution uses the strongest value plus 25% of the remaining values, excluding archetype bonuses.");
        Console.WriteLine("Production random generators are not seeded by the selection seed.");
    }

    public static void PrintTiers(Dictionary<(int Level, string Group), EquipmentItemStats> tiers, List<Item> core)
    {
        Console.WriteLine("\nEXACT TEMPLATE TIERS (random generated rolls; all core templates, not merchant frequency)");
        Console.WriteLine($"{"Tier",4} {"Type",12} {"Templates",9} {"Power/Total",22} {"Defense",22} {"Resistance",22} {"Buy",22} {"Sell",22} {"Weight",22}");

        foreach (var (key, s) in tiers.OrderBy(x => x.Key.Level).ThenBy(x => x.Key.Group))
        {
            var templates = core.Count(i => i.RequiredLevel == key.Level && GroupName(i) == key.Group);

            Console.WriteLine($"{key.Level,4} {key.Group,12} {templates,9} {s.Power,22} {s.Defense,22} {s.Resistance,22} {s.Buy,22} {s.Sell,22} {s.Weight,22}");
        }
    }

    public static void PrintAvailableTiers(Dictionary<int, List<Item>> pools, IEnumerable<DamageType> types, IEnumerable<ArmorType> slots)
    {
        Console.WriteLine("\nAVAILABLE TEMPLATE TIERS (DAO eligibility; compatible weapons include Hybrid)");

        foreach (var (level, pool) in pools.OrderBy(x => x.Key))
        {
            var groups = types.Select(t => $"{t}: {DescribeTiers(pool.OfType<Weapon>().Where(w => Compatible(w, t)))}")
                .Concat(slots.Select(t => $"{t}: {DescribeTiers(pool.OfType<Armor>().Where(a => a.ArmorType == t))}"));

            Console.WriteLine($"L{level:00} | {string.Join(" | ", groups)}");
        }
    }

    public static void PrintArmorSets(Dictionary<(int Level, string Profile), ArmorSetStats> sets)
    {
        Console.WriteLine("\nARMOR SET BENCHMARK (equipment contribution only)");
        Console.WriteLine($"{"Level",5} {"Profile",10} {"Defense",22} {"Resistance",22} {"Buy cost",22} {"Slots",18}");

        foreach (var (key, s) in sets.OrderBy(x => x.Key.Level).ThenBy(x => x.Key.Profile))
            Console.WriteLine($"{key.Level,5} {key.Profile,10} {s.Defense,22} {s.Resistance,22} {s.Cost,22} {s.Count,18}");
    }

    public static void PrintWeaponPaths(Dictionary<(int Level, DamageType Type, string Policy), EquipmentPathStats> paths)
    {
        var rows = paths.OrderBy(x => x.Key.Level).ThenBy(x => x.Key.Type).ThenBy(x => x.Key.Policy).ToList();

        Console.WriteLine("\nWEAPON PROGRESSION PATHS");
        Console.WriteLine("Net cost = purchases minus resale plus enchantment fees; excludes free starter.");
        Console.WriteLine($"{"Lvl",3} {"Type",8} {"Policy",12} {"WeaponLvl",18} {"Attack",20} {"LevelGap",18} {"FloorNet",24} {"CumulativeNet",24} {"Buys",6} {"Better%",8} {"Equal%",8} {"Worse%",8}");

        foreach (var (key, s) in rows)
        {
            Console.WriteLine($"{key.Level,3} {key.Type,8} {key.Policy,12} {s.Level,18} {s.Attack,20} {s.Gap,18} {s.NetCost,24} {s.TotalCost,24} {s.Purchases,6} {Pct(s.Better, s.Samples, "F1"),8} {Pct(s.Equal, s.Samples, "F1"),8} {Pct(s.Worse, s.Samples, "F1"),8}");
        }

        Console.WriteLine("\nWEAPON ENCHANTMENT PERFORMANCE");
        Console.WriteLine("Attempt% and BudgetSkip% are relative to all floor samples. Success% is conditional on an attempt. AttackGain and LevelGain are conditional on success.");
        Console.WriteLine("Lvl Type Attempts Successes Failures BudgetSkips Attempt% Success% BudgetSkip% | AttemptCost | SuccessCost | FailureCost | AttackGain | LevelGain");

        foreach (var (key, s) in rows.Where(x => x.Key.Policy == "EnchantGaps"))
        {
            Console.WriteLine($"{key.Level,3} {key.Type,-8} {s.Attempts,8} {s.Successes,9} {s.Failures,8} {s.BudgetSkips,11} {Pct(s.Attempts, s.Samples, "F1"),8} {Pct(s.Successes, s.Attempts, "F1"),8} {Pct(s.BudgetSkips, s.Samples, "F1"),11} | {s.UpgradeCost} | {s.SuccessfulEnchantCost} | {s.FailedEnchantCost} | {s.AttackGained} | {s.LevelsGained}");
        }

        Console.WriteLine("\nEQUIPMENT EXPENDITURE");
        Console.WriteLine("Floor totals pool expenditure across samples at this level; cumulative totals pool expenditure through this level. Do not sum cumulative totals across levels.");
        Console.WriteLine("Purchase and sale triples are conditional on purchases; enchantment cost triples are conditional on attempts or the indicated outcome.");
        Console.WriteLine("Lvl Type Policy | PurchasePrice | SaleProceeds | TotalPurchaseGold | TotalSaleGold | TotalEnchantGold | FailedEnchantGold | FloorNetGold | CumulativeNetGold | MeanFloorNet | MeanCumulativeNet");

        foreach (var (key, s) in rows)
        {
            Console.WriteLine($"{key.Level,3} {key.Type,-8} {key.Policy,-12} | {s.PurchaseCost} | {s.SaleProceeds} | {s.PurchaseCost.Sum:F2} | {s.SaleProceeds.Sum:F2} | {s.UpgradeCost.Sum:F2} | {s.FailedEnchantCost.Sum:F2} | {s.NetCost.Sum:F2} | {s.TotalCost.Sum:F2} | {Mean(s.NetCost)} | {Mean(s.TotalCost)}");
        }
    }

    public static void PrintMerchants(Dictionary<(int Level, DamageType Type), EquipmentMerchantStats> merchants)
    {
        Console.WriteLine("\nMERCHANT AVAILABILITY (one generated stock per sample)");
        Console.WriteLine("Percentages unconditional; prices conditional on availability.");
        Console.WriteLine($"{"Lvl",3} {"Type",8} {"AnyW%",8} {"ExactW%",8} {"TopTier%",9} {"BestWLevel",20} {"BestWPrice",22} {"ArmorSlots",20} {"AllSlots%",10} {"ArmorPrice",22}");

        foreach (var (key, s) in merchants.OrderBy(x => x.Key.Level).ThenBy(x => x.Key.Type))
        {
            Console.WriteLine($"{key.Level,3} {key.Type,8} {Pct(s.WeaponAvailable, s.Samples, "F1"),8} {Pct(s.ExactWeapon, s.Samples, "F1"),8} {Pct(s.HighestWeapon, s.Samples, "F1"),9} {s.WeaponLevel,20} {s.WeaponPrice,22} {s.ArmorSlots,20} {Pct(s.AllArmorSlots, s.Samples, "F1"),10} {s.ArmorPrice,22}");
        }
    }

    public static void PrintFooter()
    {
        Console.WriteLine("\nBetter%/Equal%/Worse% compare each path against its paired BuyOnly weapon roll, not damage after mitigation. BuyOnly compares against itself.");
        Console.WriteLine("BudgetSkip means the enchantment allowance was too small.");
        Console.WriteLine("No gold income, combat or merchant navigation modeled.");
        Console.WriteLine("\n================ END EQUIPMENT PROGRESSION ================");
    }
}