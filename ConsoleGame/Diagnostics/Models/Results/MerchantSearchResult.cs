namespace ConsoleGame.Diagnostics.Models.Results;

public readonly record struct MerchantSearchResult(
    MerchantSearchOutcome Outcome,
    decimal Budget,
    decimal RefreshFees,
    decimal? PurchasePrice,
    int Refreshes)
{
    public bool Found => Outcome == MerchantSearchOutcome.Found;

    public decimal TotalCost => RefreshFees + (PurchasePrice ?? 0);

    public decimal RemainingGold => Budget - TotalCost;

    public void Validate()
    {
        if (!Enum.IsDefined(Outcome))
            throw new InvalidOperationException("Invalid merchant search outcome.");

        if (Budget < 0 || RefreshFees < 0 || Refreshes < 0 || PurchasePrice is < 0)
            throw new InvalidOperationException("Invalid merchant search measurements.");

        if (Found != PurchasePrice.HasValue)
            throw new InvalidOperationException("Merchant purchase price does not reconcile with search outcome.");

        if (TotalCost > Budget)
            throw new InvalidOperationException("Merchant search exceeded its budget.");

        if (Refreshes == 0 && RefreshFees != 0)
            throw new InvalidOperationException("Refresh fees recorded without a refresh.");
    }
}