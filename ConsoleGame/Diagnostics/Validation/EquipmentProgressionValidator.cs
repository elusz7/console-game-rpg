using ConsoleGame.Diagnostics.Models.Stats.Items;
using ConsoleGame.Diagnostics.Models.Stats.Merchant;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class EquipmentProgressionValidator
{
    public static void Validate(int iterations, int maximumLevel, DamageType[] types, ArmorType[] slots,
        List<Item> core,
        Dictionary<(int Level, string Group), EquipmentItemStats> tiers,
        Dictionary<(int Level, string Profile), ArmorSetStats> sets,
        Dictionary<(int Level, DamageType Type, string Policy), EquipmentPathStats> paths,
        Dictionary<(int Level, DamageType Type), EquipmentMerchantStats> merchants)
    {
        ValidateTiers(iterations, core, tiers);
        ValidateArmorSets(iterations, maximumLevel, slots.Length, sets);
        ValidatePaths(iterations, maximumLevel, types, paths);
        ValidateMerchants(iterations, maximumLevel, types, slots.Length, merchants);
    }

    private static void ValidateTiers(int iterations, List<Item> core,
        Dictionary<(int Level, string Group), EquipmentItemStats> tiers)
    {
        var expected = core.GroupBy(i => (i.RequiredLevel, GroupName(i))).ToList();

        if (tiers.Count != expected.Count)
            throw new InvalidOperationException("Equipment tier rows do not reconcile.");

        foreach (var group in expected)
        {
            if (!tiers.TryGetValue(group.Key, out var stats))
                throw new InvalidOperationException($"Missing equipment tier {group.Key}.");

            stats.Validate(iterations, group.First() is Armor);
        }
    }

    private static void ValidateArmorSets(int iterations, int maximumLevel, int maximumSlots,
        Dictionary<(int Level, string Profile), ArmorSetStats> sets)
    {
        string[] profiles = ["Current", "Random", "Lagged"];

        if (sets.Count != checked(maximumLevel * profiles.Length))
            throw new InvalidOperationException("Armor benchmark rows do not reconcile.");

        for (var level = 1; level <= maximumLevel; level++)
        {
            foreach (var profile in profiles)
            {
                if (!sets.TryGetValue((level, profile), out var stats))
                    throw new InvalidOperationException($"Missing armor benchmark L{level}/{profile}.");

                stats.Validate(iterations, maximumSlots);
            }
        }
    }

    private static void ValidatePaths(int iterations, int maximumLevel, DamageType[] types,
        Dictionary<(int Level, DamageType Type, string Policy), EquipmentPathStats> paths)
    {
        if (paths.Count != checked(maximumLevel * types.Length * 2))
            throw new InvalidOperationException("Weapon progression rows do not reconcile.");

        foreach (var type in types)
        {
            decimal previousBuyTotal = 0;
            decimal previousEnchantTotal = 0;

            for (var level = 1; level <= maximumLevel; level++)
            {
                if (!paths.TryGetValue((level, type, "BuyOnly"), out var buy))
                    throw new InvalidOperationException($"Missing purchase path L{level}/{type}.");

                if (!paths.TryGetValue((level, type, "EnchantGaps"), out var enchant))
                    throw new InvalidOperationException($"Missing enchantment path L{level}/{type}.");

                buy.Validate(iterations);
                enchant.Validate(iterations);

                if (buy.Level.Maximum > level || enchant.Level.Maximum > level)
                    throw new InvalidOperationException($"L{level}/{type}: weapon exceeds player level.");

                if (buy.Attempts != 0 || buy.BudgetSkips != 0)
                    throw new InvalidOperationException($"L{level}/{type}: purchase-only path attempted enchantment.");

                if (buy.Equal != iterations || buy.Better != 0 || buy.Worse != 0)
                    throw new InvalidOperationException($"L{level}/{type}: baseline comparisons do not reconcile.");

                if (buy.Purchases != enchant.Purchases || buy.PurchaseCost.Sum != enchant.PurchaseCost.Sum)
                    throw new InvalidOperationException($"L{level}/{type}: paired equipment purchases do not reconcile.");

                if (level == 1 && (buy.Purchases != 0 || enchant.Purchases != 0 || enchant.Attempts != 0 ||
                    buy.TotalCost.Sum != 0 || enchant.TotalCost.Sum != 0))
                    throw new InvalidOperationException($"L{level}/{type}: free starter observations do not reconcile.");

                if (buy.TotalCost.Sum != previousBuyTotal + buy.NetCost.Sum)
                    throw new InvalidOperationException($"L{level}/{type}: cumulative purchase expenditure does not reconcile.");

                if (enchant.TotalCost.Sum != previousEnchantTotal + enchant.NetCost.Sum)
                    throw new InvalidOperationException($"L{level}/{type}: cumulative enchantment expenditure does not reconcile.");

                previousBuyTotal = buy.TotalCost.Sum;
                previousEnchantTotal = enchant.TotalCost.Sum;
            }
        }
    }

    private static void ValidateMerchants(int iterations, int maximumLevel, DamageType[] types, int maximumSlots,
        Dictionary<(int Level, DamageType Type), EquipmentMerchantStats> merchants)
    {
        if (merchants.Count != checked(maximumLevel * types.Length))
            throw new InvalidOperationException("Equipment merchant rows do not reconcile.");

        for (var level = 1; level <= maximumLevel; level++)
        {
            foreach (var type in types)
            {
                if (!merchants.TryGetValue((level, type), out var stats))
                    throw new InvalidOperationException($"Missing merchant observations L{level}/{type}.");

                stats.Validate(iterations, level, maximumSlots);
            }
        }
    }
}