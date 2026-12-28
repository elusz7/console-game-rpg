using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Diagnostics.Models.Results;

public readonly record struct MerchantRestockResult(
    Item Purchased,
    Item? Replacement,
    bool DuplicateName)
{
    public bool Replaced => Replacement != null;

    public int TierDelta => Replacement == null ? 0 : Replacement.RequiredLevel - Purchased.RequiredLevel;

    public bool SameName => Replacement != null &&
                            string.Equals(Purchased.Name, Replacement.Name, StringComparison.Ordinal);
}