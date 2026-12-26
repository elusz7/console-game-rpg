using ConsoleGame.Diagnostics.Models.Results;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Merchant;

public sealed class MerchantPurchaseChainStats
{
    public int Samples, StoppedEarly;

    public readonly Metric Count = new(), Charges = new();
    public readonly Metric Power = new(), Spend = new();
    public readonly Metric PricePerCharge = new(), GoldPerPower = new();

    public void Add(MerchantPurchaseChainResult result)
    {
        result.Validate();

        Samples++;

        Count.Add(result.Purchases);
        Charges.Add(result.Charges);
        Power.Add(result.Power);
        Spend.Add(result.Spend);

        if (result.StoppedEarly)
            StoppedEarly++;

        if (result.Charges > 0)
            PricePerCharge.Add(result.Spend / result.Charges);

        if (result.Power > 0)
            GoldPerPower.Add(result.Spend / result.Power);
    }

    public void Validate(int expectedSamples, int purchaseLimit)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Merchant purchase chain samples do not reconcile.");

        Metric[] required = [Count, Charges, Power, Spend];

        if (required.Any(m => m.Count != Samples))
            throw new InvalidOperationException("Required purchase chain observations do not reconcile.");

        if (StoppedEarly < 0 || StoppedEarly > Samples)
            throw new InvalidOperationException("Invalid purchase chain completion count.");

        if (PricePerCharge.Count > Samples || GoldPerPower.Count > Samples)
            throw new InvalidOperationException("Invalid purchase efficiency sample count.");

        if (Samples == 0) return;

        if (Count.Minimum < 0 || Count.Maximum > purchaseLimit ||
            Charges.Minimum < 0 || Power.Minimum < 0 || Spend.Minimum < 0)
            throw new InvalidOperationException("Invalid purchase chain measurements.");
    }
}