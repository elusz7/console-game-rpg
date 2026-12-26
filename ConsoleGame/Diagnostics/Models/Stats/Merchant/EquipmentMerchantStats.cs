using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Merchant;

public sealed class EquipmentMerchantStats
{
    public int Samples, WeaponAvailable, ExactWeapon, HighestWeapon, AllArmorSlots;

    public readonly Metric WeaponLevel = new(), WeaponPrice = new();
    public readonly Metric ArmorSlots = new(), ArmorPrice = new();

    public void Add(List<Item> stock, int level, DamageType type, int highestTier, int maximumSlots)
    {
        ArgumentNullException.ThrowIfNull(stock);

        Samples++;

        var candidates = stock.OfType<Weapon>().Where(w => Compatible(w, type)).ToList();
        var armor = stock.OfType<Armor>().ToList();

        if (candidates.Count > 0)
        {
            WeaponAvailable++;

            var best = candidates.OrderByDescending(w => w.RequiredLevel)
                .ThenByDescending(w => w.AttackPower)
                .First();

            WeaponLevel.Add(best.RequiredLevel);
            WeaponPrice.Add(best.GetBuyPrice());

            if (best.RequiredLevel == level) ExactWeapon++;
            if (best.RequiredLevel == highestTier) HighestWeapon++;
        }

        var distinct = armor.Select(a => a.ArmorType).Distinct().Count();

        ArmorSlots.Add(distinct);

        if (distinct == maximumSlots)
            AllArmorSlots++;

        foreach (var item in armor)
            ArmorPrice.Add(item.GetBuyPrice());
    }

    public void Validate(int expectedSamples, int level, int maximumSlots)
    {
        if (Samples != expectedSamples || ArmorSlots.Count != Samples)
            throw new InvalidOperationException("Equipment merchant samples do not reconcile.");

        if (WeaponLevel.Count != WeaponAvailable || WeaponPrice.Count != WeaponAvailable)
            throw new InvalidOperationException("Conditional weapon availability observations do not reconcile.");

        if (WeaponAvailable < 0 || WeaponAvailable > Samples ||
            ExactWeapon < 0 || ExactWeapon > WeaponAvailable ||
            HighestWeapon < 0 || HighestWeapon > WeaponAvailable ||
            AllArmorSlots < 0 || AllArmorSlots > Samples)
            throw new InvalidOperationException("Invalid equipment merchant counters.");

        if (ArmorSlots.Count > 0 && (ArmorSlots.Minimum < 0 || ArmorSlots.Maximum > maximumSlots))
            throw new InvalidOperationException("Invalid merchant armor slot coverage.");

        if (WeaponLevel.Count > 0 && (WeaponLevel.Minimum <= 0 || WeaponLevel.Maximum > level))
            throw new InvalidOperationException("Merchant weapon tier exceeds valid levels.");

        if (WeaponPrice.Count > 0 && WeaponPrice.Minimum < 0)
            throw new InvalidOperationException("Negative merchant weapon price.");
    }
}