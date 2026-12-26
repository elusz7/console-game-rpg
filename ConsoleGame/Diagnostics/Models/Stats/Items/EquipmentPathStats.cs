using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGameEntities.Models.Items;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Items;

public sealed class EquipmentPathStats
{
    public readonly Metric Level = new(), Attack = new(), Gap = new();
    public readonly Metric NetCost = new(), TotalCost = new(), UpgradeCost = new();

    public readonly Metric SuccessfulEnchantCost = new(), FailedEnchantCost = new();
    public readonly Metric LevelsGained = new(), AttackGained = new();
    public readonly Metric PurchaseCost = new(), SaleProceeds = new();

    public int Attempts, Successes, Failures, BudgetSkips, Purchases;
    public int Better, Equal, Worse, Samples;

    public void Add(Weapon weapon, int playerLevel, decimal cost, decimal totalCost, Weapon baseline)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(baseline);

        if (weapon.RequiredLevel > playerLevel)
            throw new InvalidOperationException("Weapon exceeds benchmark player level.");

        Samples++;

        Level.Add(weapon.RequiredLevel);
        Attack.Add(weapon.AttackPower);
        Gap.Add(playerLevel - weapon.RequiredLevel);

        NetCost.Add(cost);
        TotalCost.Add(totalCost);

        if (weapon.AttackPower > baseline.AttackPower) Better++;
        else if (weapon.AttackPower == baseline.AttackPower) Equal++;
        else Worse++;
    }

    public void RecordPurchase(decimal purchaseCost, decimal saleProceeds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(purchaseCost);
        ArgumentOutOfRangeException.ThrowIfNegative(saleProceeds);

        Purchases++;

        PurchaseCost.Add(purchaseCost);
        SaleProceeds.Add(saleProceeds);
    }

    public void RecordBudgetSkip()
    {
        BudgetSkips++;
    }

    public void RecordEnchantment(EnchantmentResult result)
    {
        result.Validate();

        Attempts++;

        UpgradeCost.Add(result.GoldSpent);

        if (result.Succeeded)
        {
            Successes++;

            SuccessfulEnchantCost.Add(result.GoldSpent);
            LevelsGained.Add(result.LevelsGained);
            AttackGained.Add(result.PowerGained);
        }
        else
        {
            Failures++;

            FailedEnchantCost.Add(result.GoldSpent);
        }
    }

    public void Validate(int expectedSamples)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Weapon path sample count does not reconcile.");

        Metric[] required = [Level, Attack, Gap, NetCost, TotalCost];

        if (required.Any(m => m.Count != Samples))
            throw new InvalidOperationException("Required weapon path observations do not reconcile.");

        if ((long)Better + Equal + Worse != Samples)
            throw new InvalidOperationException("Weapon comparison outcomes do not reconcile.");

        if (Attempts != Successes + Failures)
            throw new InvalidOperationException("Enchantment outcomes do not reconcile.");

        if ((long)Attempts + Purchases + BudgetSkips > Samples)
            throw new InvalidOperationException("Weapon progression actions exceed floor samples.");

        if (UpgradeCost.Count != Attempts ||
            SuccessfulEnchantCost.Count != Successes ||
            FailedEnchantCost.Count != Failures)
            throw new InvalidOperationException("Enchantment expenditure observations do not reconcile.");

        if (UpgradeCost.Sum != SuccessfulEnchantCost.Sum + FailedEnchantCost.Sum)
            throw new InvalidOperationException("Enchantment expenditure totals do not reconcile.");

        if (LevelsGained.Count != Successes || AttackGained.Count != Successes)
            throw new InvalidOperationException("Enchantment improvement observations do not reconcile.");

        if (PurchaseCost.Count != Purchases || SaleProceeds.Count != Purchases)
            throw new InvalidOperationException("Equipment purchase observations do not reconcile.");

        if (NetCost.Sum != PurchaseCost.Sum - SaleProceeds.Sum + UpgradeCost.Sum)
            throw new InvalidOperationException("Equipment net expenditure does not reconcile.");

        if (Samples == 0) return;

        if (Level.Minimum <= 0 || Attack.Minimum < 0 || Gap.Minimum < 0)
            throw new InvalidOperationException("Invalid weapon progression statistics.");
    }
}