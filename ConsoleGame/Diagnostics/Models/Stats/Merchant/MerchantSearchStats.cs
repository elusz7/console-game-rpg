using ConsoleGame.Diagnostics.Models.Results;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Merchant;

public sealed class MerchantSearchStats
{
    public int Samples, Found, Missing, Unaffordable;

    public readonly Metric Spend = new(), SuccessSpend = new();
    public readonly Metric Price = new(), Refreshes = new();
    public readonly Metric TotalSuccessCost = new(), RemainingGold = new();
    public readonly Metric FailedSearchSpend = new();

    public void Add(MerchantSearchResult result)
    {
        result.Validate();

        Samples++;

        Spend.Add(result.RefreshFees);
        Refreshes.Add(result.Refreshes);
        RemainingGold.Add(result.RemainingGold);

        switch (result.Outcome)
        {
            case MerchantSearchOutcome.Found:
                Found++;
                SuccessSpend.Add(result.RefreshFees);
                Price.Add(result.PurchasePrice!.Value);
                TotalSuccessCost.Add(result.TotalCost);
                break;

            case MerchantSearchOutcome.Missing:
                Missing++;
                FailedSearchSpend.Add(result.RefreshFees);
                break;

            case MerchantSearchOutcome.Unaffordable:
                Unaffordable++;
                FailedSearchSpend.Add(result.RefreshFees);
                break;
        }
    }

    public void Validate(int expectedSamples, decimal budget, int maximumRefreshes)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Merchant search sample count does not reconcile.");

        if (Found < 0 || Missing < 0 || Unaffordable < 0 ||
            (long)Found + Missing + Unaffordable != Samples)
            throw new InvalidOperationException("Merchant search outcomes do not reconcile.");

        if (Spend.Count != Samples || Refreshes.Count != Samples || RemainingGold.Count != Samples)
            throw new InvalidOperationException("Required merchant search observations do not reconcile.");

        if (SuccessSpend.Count != Found || Price.Count != Found || TotalSuccessCost.Count != Found)
            throw new InvalidOperationException("Successful merchant search observations do not reconcile.");

        if (FailedSearchSpend.Count != Missing + Unaffordable)
            throw new InvalidOperationException("Failed merchant search observations do not reconcile.");

        if (Spend.Sum != SuccessSpend.Sum + FailedSearchSpend.Sum)
            throw new InvalidOperationException("Merchant refresh expenditure does not reconcile.");

        if (TotalSuccessCost.Sum != SuccessSpend.Sum + Price.Sum)
            throw new InvalidOperationException("Successful purchase expenditure does not reconcile.");

        if (RemainingGold.Sum != budget * Samples - Spend.Sum - Price.Sum)
            throw new InvalidOperationException("Merchant search gold conservation failed.");

        if (Samples == 0) return;

        if (Refreshes.Minimum < 0 || Refreshes.Maximum > maximumRefreshes)
            throw new InvalidOperationException("Invalid merchant refresh count.");

        if (Spend.Minimum < 0 || Spend.Maximum > budget ||
            RemainingGold.Minimum < 0 || RemainingGold.Maximum > budget)
            throw new InvalidOperationException("Merchant search budget exceeded.");

        if (TotalSuccessCost.Count > 0 && TotalSuccessCost.Maximum > budget)
            throw new InvalidOperationException("Successful purchase exceeded merchant search budget.");
    }
}