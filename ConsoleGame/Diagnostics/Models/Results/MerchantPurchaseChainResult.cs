namespace ConsoleGame.Diagnostics.Models.Results;

public readonly record struct MerchantPurchaseChainResult(
    int Purchases,
    long Charges,
    long Power,
    decimal Spend,
    int PurchaseLimit)
{
    public bool StoppedEarly => Purchases < PurchaseLimit;

    public void Validate()
    {
        if (PurchaseLimit <= 0 || Purchases < 0 || Purchases > PurchaseLimit)
            throw new InvalidOperationException("Invalid merchant purchase chain length.");

        if (Charges < 0 || Power < 0 || Spend < 0)
            throw new InvalidOperationException("Negative merchant purchase chain measurements.");

        if (Purchases == 0 && (Charges != 0 || Power != 0 || Spend != 0))
            throw new InvalidOperationException("Purchase quantities recorded without purchases.");
    }
}