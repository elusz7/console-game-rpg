using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Items;
using ConsoleGame.Diagnostics.Models.Stats.Merchant;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEnchantmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Reporting.EquipmentProgressionReporter;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class EquipmentProgressionDiagnostic
{
    private static readonly DamageType[] WeaponTypes = [DamageType.Martial, DamageType.Magical];
    private static readonly ArmorType[] ArmorSlots = Enum.GetValues<ArmorType>();
    private static readonly string[] ArmorProfiles = ["Current", "Random", "Lagged"];

    public static void EquipmentProgressionDiagnosticLoop(IServiceProvider services, int iterations = 1000,
        int maximumLevel = 20, int selectionSeed = 42, decimal? enchantBudgetPerFloor = null,
        Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        if (enchantBudgetPerFloor is < 0)
            throw new ArgumentOutOfRangeException(nameof(enchantBudgetPerFloor));

        using var scope = services.CreateScope();

        var provider = scope.ServiceProvider;
        var dao = provider.GetRequiredService<IItemDao>();
        var factory = provider.GetRequiredService<IItemFactory>();

        var random = new System.Random(selectionSeed);
        var levels = Enumerable.Range(1, maximumLevel).ToArray();

        var core = dao.GetAllItems()
            .Where(i => i.IsCore && i.RequiredLevel >= 1 && i.RequiredLevel <= maximumLevel && i is Weapon or Armor)
            .ToList();

        var pools = levels.ToDictionary(l => l,
            l => dao.GetItemsAvailableAtLevel(l).Where(i => i is Weapon or Armor).ToList());

        PrintHeader(iterations, maximumLevel, selectionSeed, enchantBudgetPerFloor);

        var exactTierGroups = core.Select(i => (i.RequiredLevel, GroupName(i))).Distinct().Count();

        var exactTierIterations = checked(exactTierGroups * iterations);
        var armorSetIterations = checked(levels.Length * ArmorProfiles.Length * iterations);
        var merchantIterations = checked(levels.Length * iterations);
        var weaponPathIterations = checked(WeaponTypes.Length * iterations);

        var totalIterations = checked(exactTierIterations + armorSetIterations + merchantIterations + weaponPathIterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        var reporter = new DiagnosticProgressReporter("EquipmentProgression", totalIterations, progress, reportInterval);

        reporter.Report($"{maximumLevel} levels | {exactTierGroups} exact-tier groups | {ArmorProfiles.Length} armor profiles | {WeaponTypes.Length} weapon types | {totalIterations:N0} sampling iterations");

        reporter.Report($"Phase 1/4: Evaluating exact equipment tiers ({exactTierIterations:N0} iterations)...");

        var tiers = EvaluateExactTiers(core, iterations, random, reporter);

        reporter.Report($"Phase 2/4: Evaluating armor sets ({armorSetIterations:N0} iterations)...");

        var sets = EvaluateArmorSets(pools, levels, iterations, random, reporter);

        reporter.Report($"Phase 3/4: Evaluating merchant stock ({merchantIterations:N0} iterations)...");

        var merchants = EvaluateMerchantStock(factory, pools, levels, iterations, reporter);

        reporter.Report($"Phase 4/4: Evaluating weapon progression paths ({weaponPathIterations:N0} iterations)...");

        var paths = EvaluateWeaponPaths(pools, levels, iterations, random, enchantBudgetPerFloor, reporter);

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Equipment progression iteration count mismatch.");

        reporter.Report("Sampling completed. Validating equipment progression statistics...");

        EquipmentProgressionValidator.Validate(iterations, maximumLevel, WeaponTypes, ArmorSlots,
            core, tiers, sets, paths, merchants);

        // Each path starts with a supplied starter weapon (zero initial acquisition cost).
        // Net expenditure can be negative when resale proceeds exceed purchase cost.
        foreach (var type in WeaponTypes)
        foreach (var policy in new[] { "BuyOnly", "EnchantGaps" })
        {
            decimal cumulative = 0M;
            foreach (var level in levels)
            {
                var stats = paths[(level, type, policy)];
                cumulative += stats.NetCost.Sum;
                if (Math.Abs(cumulative - stats.TotalCost.Sum) > 0.000001M)
                    throw new InvalidOperationException($"L{level}: cumulative weapon expenditure does not reconcile for {type}/{policy}.");
            }
        }

        reporter.Report("Validation passed. Writing final results...");

        PrintTiers(tiers, core);
        PrintAvailableTiers(pools, WeaponTypes, ArmorSlots);
        PrintArmorSets(sets);
        PrintWeaponPaths(paths);
        PrintMerchants(merchants);

        Console.WriteLine("\nEquipment progression validation: PASSED");

        PrintFooter();

        reporter.Report($"All {reporter.Completed:N0} sampling iterations completed and passed validation.");
    }

    private static Dictionary<(int Level, string Group), EquipmentItemStats> EvaluateExactTiers(
        List<Item> core, int iterations, System.Random random, DiagnosticProgressReporter reporter)
    {
        var rows = new Dictionary<(int Level, string Group), EquipmentItemStats>();

        var groups = core.GroupBy(i => (i.RequiredLevel, GroupName(i)))
            .OrderBy(g => g.Key.RequiredLevel)
            .ThenBy(g => g.Key.Item2);

        foreach (var group in groups)
        {
            var templates = group.ToList();
            var stats = Get(rows, group.Key);

            for (var i = 0; i < iterations; i++)
            {
                var template = PickItem(templates, random)
                    ?? throw new InvalidOperationException("Missing equipment template.");

                stats.Add(GenerateItem(template));

                reporter.Advance($"Exact tiers | L{group.Key.RequiredLevel:D2} | {group.Key.Item2} | Iteration {i + 1}/{iterations}");
            }
        }

        return rows;
    }

    private static Dictionary<(int Level, string Profile), ArmorSetStats> EvaluateArmorSets(
        Dictionary<int, List<Item>> pools, int[] levels, int iterations, System.Random random,
        DiagnosticProgressReporter reporter)
    {
        var rows = new Dictionary<(int Level, string Profile), ArmorSetStats>();

        foreach (var level in levels)
        {
            foreach (var profile in ArmorProfiles)
            {
                var acquisitionLevel = profile == "Lagged" ? Math.Max(1, level - GEAR_LAG) : level;
                var pool = pools[acquisitionLevel];

                var candidates = ArmorSlots.ToDictionary(slot => slot,
                    slot => pool.OfType<Armor>().Where(a => a.ArmorType == slot).ToList());

                var stats = Get(rows, (level, profile));

                for (var i = 0; i < iterations; i++)
                {
                    var armor = new List<Armor>();

                    foreach (var slot in ArmorSlots)
                    {
                        var template = PickItem(candidates[slot], random, highest: profile == "Current");

                        if (template != null)
                            armor.Add(GenerateArmor(template));
                    }

                    stats.Add(armor);

                    reporter.Advance($"Armor sets | L{level:D2} | {profile} | Acquisition level: {acquisitionLevel} | Iteration {i + 1}/{iterations}");
                }
            }
        }

        return rows;
    }

    private static Dictionary<(int Level, DamageType Type), EquipmentMerchantStats> EvaluateMerchantStock(
        IItemFactory factory, Dictionary<int, List<Item>> pools, int[] levels, int iterations,
        DiagnosticProgressReporter reporter)
    {
        var rows = new Dictionary<(int Level, DamageType Type), EquipmentMerchantStats>();

        foreach (var level in levels)
        {
            var highest = WeaponTypes.ToDictionary(type => type,
                type => pools[level].OfType<Weapon>()
                    .Where(w => Compatible(w, type))
                    .Select(w => w.RequiredLevel)
                    .DefaultIfEmpty(0)
                    .Max());

            for (var i = 0; i < iterations; i++)
            {
                var stock = factory.CreateMerchantItems(level).ToList();

                foreach (var type in WeaponTypes)
                    Get(rows, (level, type)).Add(stock, level, type, highest[type], ArmorSlots.Length);

                reporter.Advance($"Merchant stock | L{level:D2} | Iteration {i + 1}/{iterations}");
            }
        }

        return rows;
    }

    private static Dictionary<(int Level, DamageType Type, string Policy), EquipmentPathStats> EvaluateWeaponPaths(
        Dictionary<int, List<Item>> pools, int[] levels, int iterations, System.Random random,
        decimal? enchantBudgetPerFloor, DiagnosticProgressReporter reporter)
    {
        var rows = new Dictionary<(int Level, DamageType Type, string Policy), EquipmentPathStats>();

        foreach (var type in WeaponTypes)
        {
            var starters = pools[1].OfType<Weapon>().Where(w => w.DamageType == type).ToList();

            if (starters.Count == 0)
                throw new InvalidOperationException($"No level-1 starter weapon for {type}.");

            var candidates = levels.ToDictionary(level => level,
                level => HighestTier(pools[level].OfType<Weapon>().Where(w => Compatible(w, type))));

            for (var i = 0; i < iterations; i++)
            {
                EvaluateWeaponPath(type, starters, candidates, levels, random, enchantBudgetPerFloor, rows);

                reporter.Advance($"Weapon paths | {type} | Levels 1-{levels[^1]} | BuyOnly/EnchantGaps | Path {i + 1}/{iterations}");
            }
        }

        return rows;
    }

    private static void EvaluateWeaponPath(DamageType type, List<Weapon> starters,
        Dictionary<int, List<Weapon>> candidates, int[] levels, System.Random random, decimal? enchantBudgetPerFloor,
        Dictionary<(int Level, DamageType Type, string Policy), EquipmentPathStats> rows)
    {
        var starter = PickItem(starters, random)
            ?? throw new InvalidOperationException($"Missing starter weapon for {type}.");

        var baseline = GenerateWeapon(starter);
        var enchanted = CopyWeapon(baseline);

        var inventory = new Inventory { Capacity = decimal.MaxValue };

        inventory.AddItem(enchanted);

        decimal baseTotal = 0M;
        decimal enchantTotal = 0M;

        var previousTier = baseline.RequiredLevel;

        foreach (var level in levels)
        {
            var bs = Get(rows, (level, type, "BuyOnly"));
            var es = Get(rows, (level, type, "EnchantGaps"));

            decimal baseCost = 0M;
            decimal enchantCost = 0M;

            var available = candidates[level];
            var availableTier = available.Select(w => w.RequiredLevel).DefaultIfEmpty(0).Max();

            if (level > 1 && availableTier > previousTier)
            {
                var template = PickItem(available, random)
                    ?? throw new InvalidOperationException("Missing replacement weapon template.");

                var replacement = GenerateWeapon(template);

                var purchasePrice = replacement.GetBuyPrice();
                var baselineSale = baseline.GetSellPrice();
                var enchantedSale = enchanted.GetSellPrice();

                if (purchasePrice < 0M || baselineSale < 0M || enchantedSale < 0M)
                    throw new InvalidOperationException("Negative weapon path retail or resale value.");

                baseCost = purchasePrice - baselineSale;
                enchantCost = purchasePrice - enchantedSale;

                bs.RecordPurchase(purchasePrice, baselineSale);
                es.RecordPurchase(purchasePrice, enchantedSale);

                baseline = replacement;

                inventory.RemoveItem(enchanted);

                enchanted = CopyWeapon(replacement);

                inventory.AddItem(enchanted);

                previousTier = availableTier;
            }
            else if (level > 1 && enchanted.RequiredLevel < level)
            {
                var price = enchanted.GetEnchantmentPrice();

                if (enchantBudgetPerFloor.HasValue && price > enchantBudgetPerFloor.Value)
                {
                    es.RecordBudgetSkip();
                }
                else
                {
                    inventory.Gold = price;

                    var result = ExecuteWeaponEnchantment(enchanted, inventory);

                    es.RecordEnchantment(result);

                    enchantCost = result.GoldSpent;
                }
            }

            baseTotal += baseCost;
            enchantTotal += enchantCost;

            bs.Add(baseline, level, baseCost, baseTotal, baseline);
            es.Add(enchanted, level, enchantCost, enchantTotal, baseline);
        }
    }
}